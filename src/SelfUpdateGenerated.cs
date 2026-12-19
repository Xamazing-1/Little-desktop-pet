// 小小桌宠 · 自我更新生成的扩展（默认空实现）
// 用户同意更新后，这个文件会被 data\self_update\proposal\SelfUpdateGenerated.cs 替换并重新编译。
// 只允许纯文本逻辑：不碰文件、网络、进程、注册表和界面。

using System;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace XiaoxiaoZhuochong
{
    internal static class SelfUpdateGenerated
    {
        // 额外附在聊天提示词后面的规则，最多 180 字；不需要就返回空字符串
        public static string ExtraPrompt() { return ""; }

        // 用户在本地聊天输入特殊句子时直接给一句回复；平时返回空字符串
        public static string HandleCommand(string userText) { return ""; }

        // 对模型生成的回复做最后微调；不需要改就原样返回 reply
        public static string TransformReply(string userText, string reply) { return reply; }
    }
}