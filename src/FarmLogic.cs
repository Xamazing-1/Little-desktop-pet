// 小小桌宠 · QQ农场一键长草（微信版）· 纯逻辑
// 内嵌小工具怎么启动、退出码怎么翻成她自己的话，都收在这里；
// 不引用 WPF、不碰文件系统，单元测试可以直接编。

using System;
using System.Text;

namespace XiaoxiaoZhuochong
{
    internal static class FarmLogic
    {
        // 内嵌小工具的版本：解包目录带版本号，换了新工具不会继续用旧缓存
        public const string PayloadVersion = "2.13.0";
        public const string ExeEntry = "farm/QQ农场一键长草.exe";
        public const string ExeName = "QQ农场一键长草.exe";
        public const string TemplateDir = "素材";
        public const string ShortcutDir = "shortcut";

        // 桌宠自己补的两个退出码：解包失败、进程没起来
        public const int ExitPayloadMissing = 21;
        public const int ExitStartFailed = 22;

        // 小工具真正会读的模板：缺一张就不算解包成功
        public static readonly string[] TemplateNames = new string[]
        {
            "一键务农", "一键偷取", "领取按钮", "好友图标", "拜访按钮", "回家", "进入牧场", "牧场返回", "旅行返回", "游历结算", "游历领取", "返回农场", "一键收获", "一键清理", "一键领取", "菜单按钮", "信封图标", "一键开启"
        };

        public static string TemplateEntry(string name)
        {
            return "farm/" + TemplateDir + "/" + name + ".png";
        }

        /// <summary>
        /// 组小工具的命令行：安静模式、可选只点“进入微信”、日志路径、快捷方式目录。
        /// -out 指到缓存目录，免得每次跑都把桌面快捷方式改指向解包出来的副本。
        /// </summary>
        public static string BuildArgs(bool enterOnly, string logPath, string shortcutDir)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-q");
            if (enterOnly) sb.Append(" -enter");
            if (!string.IsNullOrEmpty(logPath)) sb.Append(" -log \"").Append(logPath).Append("\"");
            if (!string.IsNullOrEmpty(shortcutDir)) sb.Append(" -out \"").Append(shortcutDir).Append("\"");
            return sb.ToString();
        }

        /// <summary>把小工具的退出码翻成一句她说得出口的话（第一人称、短句）。</summary>
        public static string ResultLine(int code, bool enterOnly)
        {
            switch (code)
            {
                case 0:
                    return enterOnly
                        ? "点好啦，微信进去了。"
                        : "已完成所有指令：农场的草拔了、礼包领了、朋友家转了，牧场也进去转了一圈。";
                case 1:
                    return "农场那边出了点小状况，日志我记下来了，晚点再试。";
                case 2:
                    return "微信的路径好像不对，我找不到它。";
                case 3:
                    return "我没找到微信……你是不是还没装呀？";
                case 4:
                    return "微信没打开成功，要不再让我试一次？";
                case 5:
                    return "没看到「进入微信」那个按钮，可能微信还没弹出来。";
                case 6:
                    return "微信停在登录那一步了，你帮我点一下「进入微信」吧。";
                case 8:
                    return "「小程序」没点开，微信可能没登录。";
                case 9:
                    return "QQ经典农场没打开，网络慢的话，再让我试一次。";
                case ExitPayloadMissing:
                    return "农场的小工具没解出来，安装可能不完整。";
                case ExitStartFailed:
                    return "农场的小工具没能启动，我记到日志里了。";
                default:
                    return "农场那边回了个我没看懂的信号（" + code + "）。";
            }
        }
    }
}
