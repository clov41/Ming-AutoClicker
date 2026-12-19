using System;
using System.Text.Json.Serialization;
using System.Text.Json;

namespace Ming_AutoClicker.Models
{
    [JsonConverter(typeof(AppLanguageJsonConverter))]
    public enum AppLanguage
    {
        System,
        SimplifiedChinese,
        English
    }

    public sealed class AppLanguageJsonConverter : JsonConverter<AppLanguage>
    {
        public override AppLanguage Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String &&
                Enum.TryParse<AppLanguage>(reader.GetString(), ignoreCase: true, out var value) &&
                Enum.IsDefined(value))
            {
                return value;
            }

            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var numeric) &&
                Enum.IsDefined(typeof(AppLanguage), numeric))
            {
                return (AppLanguage)numeric;
            }

            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                reader.Skip();

            return AppLanguage.System;
        }

        public override void Write(Utf8JsonWriter writer, AppLanguage value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(Enum.IsDefined(value) ? value.ToString() : AppLanguage.System.ToString());
        }
    }

    [Flags]
    public enum HotkeyModifierKeys : uint
    {
        None = 0,
        Alt = 1,
        Control = 2,
        Shift = 4
    }

    /// <summary>
    /// 与界面和持久化共用的热键描述，不依赖 WPF Key 枚举。
    /// </summary>
    public sealed class HotkeyGesture : IEquatable<HotkeyGesture>
    {
        public const uint F8VirtualKey = 0x77;

        public uint VirtualKey { get; set; } = F8VirtualKey;
        public HotkeyModifierKeys Modifiers { get; set; } = HotkeyModifierKeys.None;

        public static HotkeyGesture Default => new HotkeyGesture();

        public HotkeyGesture Clone()
        {
            return new HotkeyGesture
            {
                VirtualKey = VirtualKey,
                Modifiers = Modifiers
            };
        }

        public bool Equals(HotkeyGesture? other)
        {
            return other != null && VirtualKey == other.VirtualKey && Modifiers == other.Modifiers;
        }

        public override bool Equals(object? obj) => Equals(obj as HotkeyGesture);

        public override int GetHashCode() => HashCode.Combine(VirtualKey, Modifiers);
    }

    public sealed class HotkeySettings
    {
        /// <summary>
        /// 当前按所在页签切换连点或宏执行的全局热键。
        /// 后续可在此类型中增加暂停、停止等独立动作。
        /// </summary>
        public HotkeyGesture ToggleExecution { get; set; } = HotkeyGesture.Default;
    }

    public sealed class AppSettings
    {
        public int SchemaVersion { get; set; } = 2;
        public AppLanguage Language { get; set; } = AppLanguage.System;
        public HotkeySettings Hotkeys { get; set; } = new HotkeySettings();

        /// <summary>主窗口上次调整后的尺寸，从未调整过时保持空值。</summary>
        public WindowSizeSettings MainWindow { get; set; } = new WindowSizeSettings();

        /// <summary>宏编辑器窗口上次调整后的尺寸，从未调整过时保持空值。</summary>
        public WindowSizeSettings EditorWindow { get; set; } = new WindowSizeSettings();

        /// <summary>
        /// 启动时是否向 GitHub 检查新版本。默认关闭：本版本带有本地功能的改动，
        /// 官方发布的新版会覆盖这些改动，强制更新提示会让程序无法使用。
        /// 需要恢复检查时，把 settings.json 里的这个字段改成 true。
        /// </summary>
        public bool CheckForUpdates { get; set; }

        /// <summary>
        /// 开启后，宏在运行中遇到的任何错误（搜索未完成、绑定的窗口不唯一或缺失、
        /// 找图/找色未找到、模板或区域错误、动作异常等）都不会让宏停止：
        /// 当前步骤直接跳过，继续执行下一步。只有用户主动停止才会结束。
        /// 字段名沿用 AutoRestartOnFailure，以兼容旧版 settings.json。
        /// </summary>
        public bool AutoRestartOnFailure { get; set; }
    }

    /// <summary>某个窗口上次关闭时的尺寸，单位为设备无关像素。</summary>
    public sealed class WindowSizeSettings
    {
        public double Width { get; set; }
        public double Height { get; set; }

        /// <summary>上次关闭时是否处于最大化。</summary>
        public bool Maximized { get; set; }

        [JsonIgnore]
        public bool HasValue => Width > 0 && Height > 0;

        public void Set(double width, double height, bool maximized)
        {
            Width = width;
            Height = height;
            Maximized = maximized;
        }
    }
}
