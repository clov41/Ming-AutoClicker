using System.Text.Json;
using Ming_AutoClicker.Models;

namespace Ming_AutoClicker.Tests;

internal static partial class Program
{
    private static void AddSettingsTests(List<(string Name, Func<Task> Run)> tests)
    {
        tests.Add(("Window sizes survive JSON and legacy settings stay usable", WindowSizeSettingsJson));
    }

    private static Task WindowSizeSettingsJson()
    {
        var settings = new AppSettings();
        settings.MainWindow.Set(880, 940, maximized: true);
        settings.EditorWindow.Set(1024, 860, maximized: false);

        var json = JsonSerializer.Serialize(settings);
        var restored = JsonSerializer.Deserialize<AppSettings>(json)!;
        Check(restored.MainWindow.HasValue && restored.EditorWindow.HasValue);
        Equal(880d, restored.MainWindow.Width);
        Equal(940d, restored.MainWindow.Height);
        Check(restored.MainWindow.Maximized);
        Equal(1024d, restored.EditorWindow.Width);
        Equal(860d, restored.EditorWindow.Height);
        Check(!restored.EditorWindow.Maximized);

        // 旧版 settings.json 没有这两个字段，读出来应当视为“没保存过”。
        var legacy = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":2}")!;
        Check(!legacy.MainWindow.HasValue && !legacy.EditorWindow.HasValue);

        // 更新检查默认关闭：本地版本的改动不能被官方新版覆盖。
        Check(!new AppSettings().CheckForUpdates);
        Check(!legacy.CheckForUpdates);
        var enabled = JsonSerializer.Deserialize<AppSettings>(
            JsonSerializer.Serialize(new AppSettings { CheckForUpdates = true }))!;
        Check(enabled.CheckForUpdates);

        // 出错自动重跑默认关闭：不开启时保持“失败即停”的原有行为。
        Check(!new AppSettings().AutoRestartOnFailure);
        Check(!legacy.AutoRestartOnFailure);
        var autoRestart = JsonSerializer.Deserialize<AppSettings>(
            JsonSerializer.Serialize(new AppSettings { AutoRestartOnFailure = true }))!;
        Check(autoRestart.AutoRestartOnFailure);
        return Task.CompletedTask;
    }
}
