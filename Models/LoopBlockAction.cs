using System.Text.Json.Serialization;
using Ming_AutoClicker.Services;

namespace Ming_AutoClicker.Models
{
    /// <summary>
    /// 循环块标记的位置
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<LoopPart>))]
    public enum LoopPart
    {
        /// <summary>循环开始</summary>
        Start,

        /// <summary>循环结束</summary>
        End
    }

    /// <summary>
    /// 循环块标记 - 「开始」与配对的「结束」之间的所有步骤重复执行。
    /// 用一对标记圈定范围，步骤增删或上移下移都不需要重新编号。
    /// </summary>
    public class LoopBlockAction : MacroAction
    {
        /// <summary>
        /// 动作类型
        /// </summary>
        public override ActionType Type => ActionType.LoopBlock;

        /// <summary>
        /// 当前标记是循环的开始还是结束
        /// </summary>
        public LoopPart Part { get; set; } = LoopPart.Start;

        /// <summary>
        /// 循环次数，0 表示一直循环到手动停止
        /// </summary>
        public int LoopCount { get; set; } = 2;

        /// <summary>
        /// 每轮之间的间隔（毫秒）
        /// </summary>
        public int IntervalMs { get; set; } = 1000;

        /// <summary>
        /// 获取动作描述
        /// </summary>
        public override string GetDescription()
        {
            var strings = LocalizationService.Current;
            if (Part == LoopPart.End)
                return strings.GetString("MacroLoopEndDescription");

            var count = LoopCount <= 0
                ? strings.GetString("MacroUnlimitedRuns")
                : strings.Format("LoopCountText", LoopCount);
            return strings.Format("MacroLoopStartDescription", count, IntervalMs);
        }

        public override MacroAction Clone() => new LoopBlockAction
        {
            Order = Order,
            Note = Note,
            Part = Part,
            LoopCount = LoopCount,
            IntervalMs = IntervalMs
        };
    }
}
