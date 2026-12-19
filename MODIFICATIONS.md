# 修改说明 / Modifications

本仓库是上游项目 [vigosss/AutoMouseClicker](https://github.com/vigosss/AutoMouseClicker)（作者 M-ing）的衍生修改版，遵循 **GPL-3.0-only**。原项目的 `LICENSE`、`THIRD_PARTY_NOTICES.md`、`SOURCE_INFORMATION.md`、`licenses/` 以及 `Assets/Fonts/` 中的版权与许可声明均予保留。

This repository is a modified derivative of [vigosss/AutoMouseClicker](https://github.com/vigosss/AutoMouseClicker) by M-ing, distributed under **GPL-3.0-only**. The original `LICENSE`, `THIRD_PARTY_NOTICES.md`, `SOURCE_INFORMATION.md`, `licenses/`, and `Assets/Fonts/` notices are retained.

## 2026-12-19 修改内容 / Changes dated 2026-12-19

- 将每次图像搜索的时间预算由 5 秒延长到 10 秒，减少搜索未完成导致的停止。
- 将设置中的“出错时自动重跑”改为“出错时跳过当前步骤（不停止宏）”：搜索未完成、多窗口绑定、找图/找色失败、模板或区域错误及动作执行异常等原本会停止宏的情况会跳过当前步骤并继续下一步；只有主动停止热键最终结束宏。
- 检测到多窗口绑定冲突时，关闭所有符合绑定条件的窗口，并让宏从第一步重新开始运行。
- 优化图像匹配与截图路径（并行多尺度/分条/金字塔搜索、缓存与截图缓冲复用），并修复原有失败测试。
- 重做全局界面主题为浅色 macOS/Fluent 风格，重构宏工作台与编辑体验，并支持宏列表拖拽排序。
- 修复回归测试并更新文档截图。

上述修改仅为衍生版相对上游项目的改动记录；上游版权仍归原作者及其贡献者所有。