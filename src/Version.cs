// 小小桌宠 · 版本号（唯一来源）
// 改版本只改这一个文件：exe 的文件属性、托盘菜单「运行状态」、安装包名都以这里为准。
// v1.0.0 = 前七轮优化（性能/架构/资源/稳定性/业务逻辑/前端体验 + 可维护性）的合并成果；
// v1.0.2 = 在当前基础上的发布收口；v1.0.2 = 走路到屏幕边缘先刹停、原地转身再迈步。

using System.Reflection;

[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]
[assembly: AssemblyInformationalVersion("v1.0.2")]

namespace XiaoxiaoZhuochong
{
    internal static class AppInfo
    {
        public const string Version = "v1.0.2";
        public const string Name = "小小桌宠";
    }
}
