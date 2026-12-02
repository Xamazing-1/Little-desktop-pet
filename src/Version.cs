// 小小桌宠 · 版本号（唯一来源）
// 改版本只改这一个文件：exe 的文件属性、托盘菜单「运行状态」、安装包名都以这里为准。
// v1.0.0 = 前七轮优化（性能/架构/资源/稳定性/业务逻辑/前端体验 + 可维护性）的合并成果；
// v1.0.1 = 可维护性收口；v1.0.2 = 走路到屏幕边缘先刹停、原地转身再迈步；
// v1.1.0 = 新增可输入文字的蕾丝对话框 + 本地 DeepSeek-R1-Distill-Qwen-7B 智能对话；v1.1.1 = 回答改到头顶语音气泡，面板收成居中的大字号输入条；v1.1.2 = 面板默认收起、右键唤出、右上角可关闭，输入字体改成和气泡一致、字号降到 2/3；v1.1.3 = 右键菜单新增「让她坐下／让她站起来」，坐下后保持坐姿不动，站起来恢复自动走动；v1.1.4 = 坐下可以打断走路/抱狐狸/摸头，坐起动作帧边缘清理干净；v1.1.5 = 坐起动作与坐姿配色对齐站立常态，坐姿影子收到身体下方；v1.1.6 = 坐姿影子再贴近身体，裙摆到影子的间距压到约 5px；v1.2.0 = 对话重做：初次设定、长期记忆、对话与人设菜单；v1.2.1 = 记忆梯度：7天级/15天级/暂时永久级/暂时遗忘，按提到次数晋级、按时间衰减和清理。

using System.Reflection;

[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]
[assembly: AssemblyInformationalVersion("v1.2.1")]

namespace XiaoxiaoZhuochong
{
    internal static class AppInfo
    {
        public const string Version = "v1.2.1";
        public const string Name = "小小桌宠";
    }
}


